using Godot;
using TrackGen.Core.Meshing;

namespace TrackGen.Game;

/// <summary>
/// Automated checks from the command line, after "--":
/// --seed=1 --spa --quality=high --view=corner:3 (or ride) --colour=speed --screenshot=C:/file.png --benchmark --controls
/// </summary>
public partial class Main
{
    private async void RunChecks(Dictionary<string, string> args)
    {
        if (!args.ContainsKey("screenshot") && !args.ContainsKey("benchmark") && !args.ContainsKey("controls"))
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

        string view = args.GetValueOrDefault("view", "");
        if (view.StartsWith("corner:", StringComparison.Ordinal))
        {
            _camera.GoToCorner(int.Parse(view["corner:".Length..]) - 1);
        }
        else if (view == "ride")
        {
            _camera.ToggleRide();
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
            NewTrack();
            await Measure("new track");
        }

        if (args.ContainsKey("controls"))
        {
            await CheckControls();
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
