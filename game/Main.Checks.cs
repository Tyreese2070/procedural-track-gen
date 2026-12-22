using Godot;
using TrackGen.Core.Meshing;
using TrackGen.Core.Storage;

namespace TrackGen.Game;

/// <summary>
/// Automated checks from the command line, after "--":
/// --seed=1 --spa --quality=high --view=corner:3 (or ride, at:250:9, prop:Truck:0:-20:5) --colour=speed --screenshot=C:/file.png --benchmark --controls
/// --time=evening picks the light, --terrain=beach the surroundings, --clean hides everything but the scene
/// --edit=4 selects a corner, --edit=draw opens the drawing page, --editing checks all the editing tools, --testing=C:/folder the track test, leaving its files and pictures there
/// </summary>
public partial class Main
{
    private async void RunChecks(Dictionary<string, string> args)
    {
        if (!args.ContainsKey("screenshot") && !args.ContainsKey("benchmark") && !args.ContainsKey("controls") && !args.ContainsKey("testing"))
        {
            return;
        }

        while (_view.Model is null)
        {
            await Frames(1);
        }

        if (args.TryGetValue("colour", out string? colour))
        {
            _view.SetColour(Enum.Parse<RoadColour>(colour, ignoreCase: true));
        }

        if (args.ContainsKey("clean"))
        {
            _screen.Visible = false;
            _view.ShowLine(false);
            _view.ShowNumbers(false);
        }

        string view = args.GetValueOrDefault("view", "");
        if (view.StartsWith("corner:", StringComparison.Ordinal))
        {
            _camera.GoToCorner(int.Parse(view["corner:".Length..]) - 1);
        }
        else if (view == "ride")
        {
            _camera.ToggleRide();
        }
        else if (view.StartsWith("at:", StringComparison.Ordinal))
        {
            // --view=at:250:9 looks along the lap from 9 metres above the road, 250 metres round.
            string[] parts = view.Split(':');
            double from = double.Parse(parts[1]), above = double.Parse(parts[2]);
            var eye = _view.Model.OnRacingLine(from, above);
            _camera.ProcessMode = ProcessModeEnum.Disabled;
            _camera.LookAtFromPosition(eye, _view.Model.OnRacingLine(from + 45, 0));
        }

        else if (view.StartsWith("plant:", StringComparison.Ordinal))
        {
            // --view=plant:TallFir:3:18 looks at the fourth tall fir of the near woods from 18 metres away.
            string[] parts = view.Split(':');
            var plant = _view.Model.Planting.Plants.Where(p => $"{p.Kind}" == parts[1]).ElementAt(int.Parse(parts[2]));
            var foot = TrackView.ToGodot(plant.X, plant.Y, plant.Z);
            _camera.ProcessMode = ProcessModeEnum.Disabled;
            _camera.LookAtFromPosition(foot + new Vector3(float.Parse(parts[3]), 2, 0), foot + new Vector3(0, plant.Height * 0.45f, 0));
        }

        else if (view.StartsWith("bridge:", StringComparison.Ordinal))
        {
            // --view=bridge:-60:4 looks along the lower road at the bridge, from 60 metres before it and 4 metres up.
            string[] parts = view.Split(':');
            double below = _view.Model.Track.Bridge!.Value.Lower;
            _camera.ProcessMode = ProcessModeEnum.Disabled;
            _camera.LookAtFromPosition(_view.Model.OnRacingLine(below + double.Parse(parts[1]), double.Parse(parts[2])), _view.Model.OnRacingLine(below, 4));
        }

        else if (view.StartsWith("prop:", StringComparison.Ordinal))
        {
            // --view=prop:Grandstand:2:-25:6 looks at the third grandstand from 25 metres in front of it and 6 metres up.
            string[] parts = view.Split(':');
            var prop = _view.Model.Trackside.Props.Where(p => $"{p.Kind}" == parts[1]).ElementAt(int.Parse(parts[2]));
            var (x, y) = prop.At(6 / prop.ScaleX, double.Parse(parts[3]) / prop.ScaleY);
            _camera.ProcessMode = ProcessModeEnum.Disabled;
            _camera.LookAtFromPosition(TrackView.ToGodot(x, y, prop.Z + double.Parse(parts[4])), TrackView.ToGodot(prop.X, prop.Y, prop.Z + 2));
        }

        else if (view == "sea" && _view.Model.Meshes.FirstOrDefault(m => m.Kind == MeshKind.Sea) is { } sea)
        {
            var near = (TrackView.ToGodot(sea.Positions[0], sea.Positions[1], sea.Positions[2]) + TrackView.ToGodot(sea.Positions[3], sea.Positions[4], sea.Positions[5])) / 2;
            var far = (TrackView.ToGodot(sea.Positions[6], sea.Positions[7], sea.Positions[8]) + TrackView.ToGodot(sea.Positions[9], sea.Positions[10], sea.Positions[11])) / 2;
            var away = (far - near).Normalized();
            _camera.ProcessMode = ProcessModeEnum.Disabled;
            var eye = near - (away * 20);
            eye.Y = (float)_view.Model.Ground.Height(eye.X, eye.Z) + 14;
            _camera.LookAtFromPosition(eye, near + (away * 260) + (away.Cross(Vector3.Up) * 260));
        }

        else if (view.StartsWith("car:", StringComparison.Ordinal))
        {
            // --view=car:-3:1:2 looks at the car from 3 metres to its left, 1 up and 2 behind.
            float[] from = [.. view.Split(':').Skip(1).Select(float.Parse)];
            await Frames(2);
            _camera.ProcessMode = ProcessModeEnum.Disabled;
            _camera.LookAtFromPosition(_car.GlobalTransform * new Vector3(from[0], from[1], from[2]), _car.GlobalTransform * new Vector3(0, 0.45f, 0));
        }

        if (args.TryGetValue("edit", out string? corner))
        {
            StartEditing();
            if (corner == "draw")
            {
                _editor.StartDrawing();
            }
            else if (corner.Length > 0)
            {
                _editor.Select(int.Parse(corner) - 1);
            }
        }

        if (args.TryGetValue("drive", out string? seconds))
        {
            // The computer drives for a while. --drive=30 --camera=1 waits 30 seconds, with the second camera.
            StartDriving();
            _drive.Automatic = true;
            for (int i = 0; i < int.Parse(args.GetValueOrDefault("camera", "0")); i++)
            {
                _drive.NextView();
            }

            await ToSignal(GetTree().CreateTimer(double.Parse(seconds)), Godot.Timer.SignalName.Timeout);
        }

        await Frames(view == "ride" ? 180 : 20);
        if (args.TryGetValue("screenshot", out string? path))
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            GD.Print($"Screenshot: {GetViewport().GetTexture().GetImage().SavePng(path)}");
        }

        if (args.ContainsKey("benchmark"))
        {
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            await Frames(60);
            await Measure("overview");
            _camera.ToggleRide();
            await Measure("ride");
            _camera.ToggleRide();
            _drive.Automatic = true;
            _drive.Begin(_view.Model);
            _drive.NextView();
            _drive.NextView();
            await Measure("cockpit");
            _drive.End();
            _camera.MakeCurrent();
            NewTrack();
            await Measure("new track");
        }

        if (args.ContainsKey("editing"))
        {
            await CheckEditing();
        }

        if (args.ContainsKey("controls"))
        {
            await CheckControls();
        }

        if (args.ContainsKey("testing"))
        {
            await CheckTesting(args["testing"]);
        }

        GetTree().Quit();
    }

    /// <summary>Presses real keys and buttons and checks that the right thing happens.</summary>
    private async Task CheckControls()
    {
        void Report(string what, bool ok) => GD.Print($"{(ok ? "OK  " : "FAIL")} {what}");
        void Press(Key key, bool down) => Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = key, Keycode = key, Pressed = down });
        void Mouse(MouseButton button, bool down, Vector2 at) =>
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = button, Pressed = down, Position = at, GlobalPosition = at });
        async Task Tap(Key key)
        {
            Press(key, true);
            await Frames(3);
            Press(key, false);
            await Frames(3);
        }

        async Task Ready(TrackModel? old)
        {
            for (int i = 0; i < 6000 && ReferenceEquals(_view.Model, old); i++)
            {
                await Frames(1);
            }
        }

        var open = GetViewport().GetVisibleRect().Size * new Vector2(0.6f, 0.5f);
        var before = _camera.Position;
        await Tap(Key.Period);
        Report("Next corner moves the camera", _camera.Position.DistanceTo(before) > 50);

        foreach (var (key, name) in new[] { (Key.W, "W"), (Key.D, "D"), (Key.E, "E") })
        {
            before = _camera.Position;
            Press(key, true);
            await ToSignal(GetTree().CreateTimer(0.4), Godot.Timer.SignalName.Timeout);
            Press(key, false);
            await Frames(2);
            Report($"{name} flies", _camera.Position.DistanceTo(before) > 5);
        }

        foreach (var (button, name) in new[] { (MouseButton.Right, "Right mouse looks around"), (MouseButton.Middle, "Middle mouse orbits") })
        {
            await ToSignal(GetTree().CreateTimer(1), Godot.Timer.SignalName.Timeout); // let the camera glide to a stop
            var (place, turn) = (_camera.Position, _camera.Rotation);
            Mouse(button, true, open);
            await Frames(3);
            Input.ParseInputEvent(new InputEventMouseMotion { Relative = new Vector2(120, 10), Position = open, GlobalPosition = open });
            await Frames(3);
            Mouse(button, false, open);
            await Frames(3);
            bool moved = _camera.Position.DistanceTo(place) > 1;
            Report($"{name} (moved {_camera.Position.DistanceTo(place):F2} m, turned {_camera.Rotation.Y - turn.Y:F2})", Math.Abs(_camera.Rotation.Y - turn.Y) > 0.1 && moved == (button == MouseButton.Middle));
        }

        float speed = _camera.FlySpeed;
        Mouse(MouseButton.WheelUp, true, open);
        await Frames(3);
        Report("Wheel changes fly speed", _camera.FlySpeed > speed);

        await Tap(Key.R);
        before = _camera.Position;
        await Frames(60);
        Report("R rides the lap", _camera.Riding && _camera.Position.DistanceTo(before) > 1);
        await Tap(Key.F);
        Report("F returns to the overview", !_camera.Riding && _camera.Position.Y > 300);

        before = _camera.Position;
        var map = _map.GetGlobalRect().GetCenter();
        Mouse(MouseButton.Left, true, map);
        await Frames(3);
        Mouse(MouseButton.Left, false, map);
        await Frames(3);
        Report("Clicking the map moves the camera", _camera.Position.DistanceTo(before) > 50);

        var old = _view.Model;
        await Tap(Key.N);
        await Ready(old);
        Report("N makes a new track", !ReferenceEquals(old, _view.Model));

        // Several quick requests: only the last one may appear.
        old = _view.Model;
        foreach (string seed in new[] { "a", "b", "c", "last" })
        {
            _panel.Seed = seed;
            Start(spa: false);
            await Frames(4);
        }

        await Ready(old);
        Report("Only the newest request is shown", _view.Model!.Track.Seed == "last");
        old = _view.Model;
        Start(spa: true);
        await Ready(old);
        Report("Real Spa loads", _spa && _view.Model!.Track.Corners.Count == 19);

        await Tap(Key.H);
        Report("H hides the panels", !_screen.Visible);
        await Tap(Key.H);

        // Save, change to another track, and open the saved one again.
        old = _view.Model;
        _panel.Seed = "kept";
        Start(spa: false);
        await Ready(old);
        var kept = _view.Model!;
        string file = Path.Combine(Path.GetTempPath(), $"trackgen-check-{Guid.NewGuid():N}{TrackFile.Extension}");
        SaveTrack(file);
        Start(spa: true);
        await Ready(kept);
        old = _view.Model;
        OpenTrack(file);
        await Ready(old);
        File.Delete(file);
        Report("Saved track opens again", _view.Model!.Track.LapTime == kept.Track.LapTime && _panel.Seed == "kept");

        await Tap(Key.Enter);
        Report("Enter starts driving", _drive.Active && !_panel.Visible);
        async Task Hold(Key key, double time)
        {
            Press(key, true);
            await ToSignal(GetTree().CreateTimer(time), Godot.Timer.SignalName.Timeout);
            Press(key, false);
            await Frames(2);
        }

        await Hold(Key.W, 3);
        double fast = _drive.State.Speed;
        Report($"W accelerates ({fast * 3.6:F0} km/h)", fast > 25);
        Report("Lap timer starts at the line", _drive.Timer!.Running);
        double heading = _drive.State.Heading;
        await Hold(Key.D, 0.4);
        Report("D steers right", _drive.State.Heading > heading + 0.02);
        await Hold(Key.S, 1);
        Report("S brakes", _drive.State.Speed < fast * 0.7);
        await Tap(Key.Backspace);
        Report("Backspace puts the car back", _drive.State.Speed < 1 && !_drive.OffTrack);
        await Tap(Key.C);
        await Tap(Key.C);
        await Tap(Key.C);
        if (Pad.Connected)
        {
            await CheckController(Report);
        }

        await Tap(Key.Escape);
        Report("Esc stops driving", !_drive.Active && _panel.Visible && _camera.Current);
    }

    /// <summary>Plays controller input through the game. The car must be on the track, with driving switched on.</summary>
    private async Task CheckController(Action<string, bool> report)
    {
        int device = Input.GetConnectedJoypads()[0];
        async Task Hold(JoyAxis axis, float amount, double time)
        {
            Input.ParseInputEvent(new InputEventJoypadMotion { Device = device, Axis = axis, AxisValue = amount });
            await ToSignal(GetTree().CreateTimer(time), Godot.Timer.SignalName.Timeout);
        }

        int gaps = _drive.Audio.Gaps;
        await Hold(JoyAxis.TriggerRight, 1, 2.5);
        report($"R2 accelerates ({_drive.State.Speed * 3.6:F0} km/h)", _drive.State.Speed > 25);
        double heading = _drive.State.Heading;
        await Hold(JoyAxis.LeftX, -1, 0.5);
        report("Left stick steers left", _drive.State.Heading < heading - 0.02);
        await Hold(JoyAxis.LeftX, 0, 0.4);
        await Hold(JoyAxis.TriggerRight, 0, 0);
        await Hold(JoyAxis.TriggerLeft, 1, 0.6);
        report($"The controller vibrates under hard braking (fine haptics: {_drive.FineHaptics})", _drive.FineHaptics || Input.IsJoyVibrating(device));
        await Hold(JoyAxis.TriggerLeft, 0, 0.1);
        float heard = Mathf.DbToLinear(AudioServer.GetBusPeakVolumeLeftDb(0, 0));
        report($"The car can be heard (peak {heard:F2}, {_drive.Audio.Gaps - gaps} gaps)", heard > 0.01 && _drive.Audio.Gaps == gaps);
    }

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    private async Task Measure(string what)
    {
        var times = new List<double>();
        ulong last = Time.GetTicksUsec(), end = last + 5_000_000;
        while (last < end)
        {
            await Frames(1);
            ulong now = Time.GetTicksUsec();
            times.Add((now - last) / 1000.0);
            last = now;
        }

        times.Sort();
        GD.Print($"{what}: average {times.Count / 5.0:F0} fps, 99% of frames under {times[(int)(times.Count * 0.99)]:F1} ms, worst {times[^1]:F0} ms");
    }
}
