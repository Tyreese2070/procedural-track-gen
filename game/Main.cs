using System.Diagnostics;
using Godot;
using TrackGen.Core.Generation;
using TrackGen.Core.Land;
using TrackGen.Core.Meshing;
using TrackGen.Core.Sound;
using TrackGen.Core.Storage;
using TrackGen.Core.Track;

namespace TrackGen.Game;

public enum Quality
{
    Low,
    Medium,
    High,
}

/// <summary>Connects the generator, the 3D view, the camera and the panels.</summary>
public partial class Main : Node3D
{
    private const string SpaFile = "res://data/spa.json";
    private const string SettingsFile = "user://settings.cfg";
    private const string Help =
        "Right mouse: look    WASD: fly    Q/E: down/up    Shift: faster    Wheel: fly speed    Middle mouse: orbit\n" +
        "Enter: drive    Tab: edit    F: overview    , and . : previous/next corner    R: ride a lap    N: new track    H: hide panels    F11: full screen";

    private readonly TrackView _view = new();
    private readonly FlyCamera _camera = new() { Near = 0.3f, Far = 9000, Fov = 60, Current = true, ProcessPriority = -1 };
    private readonly CarModel _car = new();
    private readonly DriveMode _drive;
    private readonly DriveHud _hud;
    private readonly ControlPanel _panel = new();
    private readonly TrackEditor _editor;
    private readonly EditPanel _editPanel;
    private readonly TrackMap _map = new() { Size = new Vector2(280, 220) };
    private readonly CanvasLayer _screen = new();
    private readonly Label _status = Ui.Text("");
    private readonly Daylight _daylight = new();
    private readonly ConfigFile _settings = new();
    private CancellationTokenSource _work = new();
    private bool _spa;
    private bool _warm;
    private Terrain _terrain;

    public Main()
    {
        _drive = new DriveMode(_car);
        _hud = new DriveHud(_drive);
        _editor = new TrackEditor(_camera);
        _editPanel = new EditPanel(_editor);
    }

    public override void _Ready()
    {
        var args = OS.GetCmdlineUserArgs()
            .Select(a => a.TrimStart('-').Split('=', 2))
            .ToDictionary(a => a[0], a => a.Length > 1 ? a[1] : "");

        AddChild(_daylight);
        AddChild(_view);
        AddChild(_camera);
        AddChild(_car);
        _car.MirrorLight = _daylight.Plain;
        AddChild(_drive);
        AddChild(_screen);

        _settings.Load(SettingsFile);
        int saved = _settings.GetValue("graphics", "quality", (int)Quality.Medium).AsInt32();
        var quality = args.TryGetValue("quality", out string? asked)
            ? Enum.Parse<Quality>(asked, ignoreCase: true)
            : (Quality)Math.Clamp(saved, 0, 2);
        var time = args.TryGetValue("time", out string? hour)
            ? Enum.Parse<TimeOfDay>(hour, ignoreCase: true)
            : (TimeOfDay)Math.Clamp(_settings.GetValue("graphics", "time", 0).AsInt32(), 0, 2);
        _terrain = args.TryGetValue("terrain", out string? around)
            ? Enum.Parse<Terrain>(around, ignoreCase: true)
            : (Terrain)Math.Clamp(_settings.GetValue("graphics", "terrain", 0).AsInt32(), 0, 3);
        BuildScreen(quality, time);
        _daylight.Show(time);
        SetQuality(quality);

        _panel.Seed = args.GetValueOrDefault("seed", "1");
        _panel.Feature = Enum.Parse<TrackGen.Core.Generation.TrackFeature>(args.GetValueOrDefault("feature", "None"), ignoreCase: true);
        Start(spa: args.ContainsKey("spa"));
        RunChecks(args);
    }

    public override void _Process(double delta)
    {
        Pad.Refresh();
        if (_drive.Active)
        {
            _driveTime += delta;
            _status.Text = $"{(_driveTime < HelpTime ? DriveHelp + (_trying is null ? "" : TestHelp) : "")}{Engine.GetFramesPerSecond():F0} fps";
            return;
        }

        if (_view.Model is not null)
        {
            _car.Place(_view.Model, _camera.CarDistance);
        }

        if (_editor.Active)
        {
            _status.Text = $"{Engine.GetFramesPerSecond():F0} fps\n{EditHelp}";
            return;
        }

        if (Testing)
        {
            _status.Text = $"{Engine.GetFramesPerSecond():F0} fps\nD-pad: move    Cross: choose    Circle: back    Or use the mouse";
            return;
        }

        string mode = _camera.Riding
            ? $"Riding at {_camera.RideSpeed * 3.6:F0} km/h (fly to stop)"
            : $"Fly speed {_camera.FlySpeed:F0} m/s";
        _status.Text = $"{Engine.GetFramesPerSecond():F0} fps    {mode}\n{Help}";
    }

    public override void _UnhandledInput(InputEvent input)
    {
        switch (input)
        {
            case InputEventKey { Pressed: true, Echo: false } key:
                if (!_editor.Active || _drive.Active || !OnEditKey(key))
                {
                    OnKey(key.PhysicalKeycode);
                }

                break;
            case InputEventJoypadButton { Pressed: true } button:
                OnButton(button.ButtonIndex);
                break;
            case InputEventMouseButton { Pressed: true }:
                GetViewport().GuiReleaseFocus(); // clicking the view stops typing in the seed box
                break;
        }
    }

    public override void _ExitTree()
    {
        _work.Cancel();
        _drive.Recorder?.GiveUp(); // keeps the lap being driven when the window is closed
        _testFolder?.Finish();
    }

    private void OnKey(Key key)
    {
        if (_drive.Active && key is not (Key.H or Key.F11))
        {
            OnDriveKey(key);
            return;
        }

        if (Testing && key is not (Key.H or Key.F11 or Key.F))
        {
            if (key == Key.Escape)
            {
                BackInTest();
            }

            return; // the test panel is in charge
        }

        switch (key)
        {
            case Key.Enter:
                StartDriving();
                break;
            case Key.Tab:
                StartEditing();
                break;
            case Key.F:
                _camera.Overview();
                break;
            case Key.Period:
                _camera.StepCorner(1);
                break;
            case Key.Comma:
                _camera.StepCorner(-1);
                break;
            case Key.R:
                _camera.ToggleRide();
                break;
            case Key.N:
                NewTrack();
                break;
            case Key.H:
                _screen.Visible = !_screen.Visible;
                break;
            case Key.F11:
                bool full = DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen;
                DisplayServer.WindowSetMode(full ? DisplayServer.WindowMode.Windowed : DisplayServer.WindowMode.Fullscreen);
                break;
        }
    }

    private void OnButton(JoyButton button)
    {
        if (_drive.Active)
        {
            OnDriveButton(button);
            return;
        }

        if (Testing)
        {
            if (button == JoyButton.B)
            {
                BackInTest();
            }

            return;
        }

        switch (button)
        {
            case JoyButton.A when _editor.Active:
                DriveHere();
                break;
            case JoyButton.Y when _editor.Active:
                break; // would throw the edit away
            case JoyButton.A:
                StartDriving();
                break;
            case JoyButton.DpadDown:
                StartEditing();
                break;
            case JoyButton.DpadRight:
                _camera.StepCorner(1);
                break;
            case JoyButton.DpadLeft:
                _camera.StepCorner(-1);
                break;
            case JoyButton.DpadUp:
                _camera.Overview();
                break;
            case JoyButton.X:
                _camera.ToggleRide();
                break;
            case JoyButton.Y:
                NewTrack();
                break;
        }
    }

    private void BuildScreen(Quality quality, TimeOfDay time)
    {
        bool rumble = _settings.GetValue("controller", "rumble", true).AsBool();
        bool triggers = _settings.GetValue("controller", "triggers", true).AsBool();
        _drive.Audio.Loudness = Math.Clamp(_settings.GetValue("sound", "loudness", 0.7).AsDouble(), 0, 1);
        _drive.Audio.Voice = (EngineVoice)Math.Clamp(_settings.GetValue("sound", "voice", 0).AsInt32(), 0, 2);
        (_drive.Rumble, _drive.TriggerEffects) = (rumble ? 1 : 0, triggers);
        _panel.Build(quality, time, _terrain, hasSpa: Godot.FileAccess.FileExists(SpaFile), rumble, triggers, _drive.Audio.Loudness, _drive.Audio.Voice);
        _panel.LoudnessChanged += v =>
        {
            _drive.Audio.Loudness = v;
            Remember("sound", "loudness", v);
        };
        _panel.VoiceChanged += v =>
        {
            _drive.Audio.Voice = v;
            Remember("sound", "voice", (int)v);
        };
        _panel.RumbleToggled += on =>
        {
            _drive.Rumble = on ? 1 : 0;
            Remember("controller", "rumble", on);
        };
        _panel.TriggersToggled += on =>
        {
            _drive.TriggerEffects = on;
            Remember("controller", "triggers", on);
        };
        _panel.Position = new Vector2(16, 16);
        _panel.Changed += () => Start(spa: false);
        _panel.NewTrack += NewTrack;
        _panel.SpaPressed += () => Start(spa: !_spa);
        _panel.DrivePressed += StartDriving;
        _panel.EditPressed += StartEditing;
        _panel.SavePressed += AskSave;
        _panel.OpenPressed += AskOpen;
        _panel.ColourChanged += _view.SetColour;
        _panel.LineToggled += _view.ShowLine;
        _panel.NumbersToggled += _view.ShowNumbers;
        _panel.TerrainChanged += t =>
        {
            _terrain = t;
            Remember("graphics", "terrain", (int)t);
            if (_view.Model is { } model)
            {
                Show(_ => model.Track, _spa, sameTrack: true);
            }
        };
        _panel.TimeChanged += t =>
        {
            _daylight.Show(t);
            Remember("graphics", "time", (int)t);
        };
        _panel.QualityChanged += q =>
        {
            SetQuality(q);
            Remember("graphics", "quality", (int)q);
        };
        BuildEditor();
        BuildTest();
        _screen.AddChild(_editor);
        _screen.AddChild(_panel);
        _screen.AddChild(_editPanel);
        _screen.AddChild(_hud);

        _map.Camera = _camera;
        _map.Clicked += _camera.MoveOver;
        _screen.AddChild(_map);
        _map.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight, Control.LayoutPresetMode.KeepSize, 16);

        _status.HorizontalAlignment = HorizontalAlignment.Right;
        _status.GrowVertical = Control.GrowDirection.Begin;
        _status.MouseFilter = Control.MouseFilterEnum.Ignore;
        _status.AddThemeConstantOverride("outline_size", 5);
        _status.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.7f));
        _screen.AddChild(_status);
        _status.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomWide, Control.LayoutPresetMode.Minsize, 14);
    }

    private void Remember(string section, string name, Variant value)
    {
        _settings.SetValue(section, name, value);
        _settings.Save(SettingsFile);
    }

    private void NewTrack()
    {
        _panel.Seed = (GD.Randi() % 1_000_000).ToString();
        Start(spa: false);
    }

    private void Start(bool spa)
    {
        var (seed, weights) = (_panel.Seed, _panel.Weights);
        string? survey = spa ? Godot.FileAccess.GetFileAsString(SpaFile) : null;
        Show(cancel => survey is null ? TrackGenerator.Generate(seed, weights, cancel) : SurveyedCircuit.Load(survey), spa);
    }

    /// <summary>
    /// Makes and shows a track. The work happens in the background, so the view never freezes, and a newer request
    /// replaces an older one.
    /// </summary>
    /// <param name="make">Makes the track, away from the main thread.</param>
    /// <param name="spa">This is the real Spa.</param>
    /// <param name="opened">This comes from a file.</param>
    /// <param name="sameTrack">Only its surroundings changed, so the camera stays where it is.</param>
    /// <param name="shown">Called once the track is on screen.</param>
    /// <param name="edited">This is the track being edited, so the camera stays where it is.</param>
    private async void Show(Func<CancellationToken, Circuit?> make, bool spa, bool opened = false, bool edited = false, bool sameTrack = false, Action? shown = null)
    {
        _work.Cancel();
        _work = new CancellationTokenSource();
        var cancel = _work.Token;
        _panel.SetBusy(true);
        var terrain = _terrain;
        try
        {
            var clock = Stopwatch.StartNew();
            var (model, plants) = await Task.Run(
                () =>
                {
                    var track = make(cancel);
                    if (track is not null && !opened)
                    {
                        track.Terrain = terrain; // opened tracks keep their own
                    }

                    var made = track is null ? null : TrackMeshBuilder.Build(track, cancel);
                    if (made is not null && !_warm)
                    {
                        _warm = true;
                        DriveMode.WarmUp(made);
                    }

                    return (made, made is null ? [] : PlantView.Arrange(made.Planting));
                },
                cancel);
            cancel.ThrowIfCancellationRequested();
            if (model is null)
            {
                Say("No track fits these settings. Try a longer lap or fewer corners.");
            }
            else
            {
                double ready = clock.Elapsed.TotalMilliseconds;
                _spa = spa;
                StopDriving();
                _view.Display(model, plants);
                if (edited)
                {
                    _camera.Refresh(model);
                    _editor.SetModel(model);
                    KeepLastEdit(model.Track);
                }
                else if (sameTrack)
                {
                    _camera.Refresh(model);
                }
                else
                {
                    _camera.SetModel(model);
                    FinishEditing();
                }

                _car.WarmUp();
                _map.SetTrack(model.Track);
                _panel.ShowFacts(model.Track, spa);
                if (opened)
                {
                    _panel.ShowRecipe(model.Track);
                    _terrain = model.Track.Terrain;
                    _panel.Terrain = _terrain;
                }

                GD.Print($"{model.Track.Name}: {ready:F0} ms in the background, {clock.Elapsed.TotalMilliseconds - ready:F0} ms to show");
                shown?.Invoke();
            }

            _panel.SetBusy(false);
        }
        catch (OperationCanceledException)
        {
            // Replaced by a newer request, which now owns the progress bar.
        }
        catch (Exception problem) when (opened && problem is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            _panel.SetBusy(false);
            Say($"Could not open the track. {problem.Message}");
        }
        catch (Exception problem)
        {
            GD.PushError(problem.ToString());
            _panel.SetBusy(false);
            Say("Something went wrong while making this track.");
        }
    }

    private void SetQuality(Quality quality)
    {
        var view = GetViewport();
        view.Msaa3D = quality switch
        {
            Quality.Low => Viewport.Msaa.Disabled,
            Quality.Medium => Viewport.Msaa.Msaa2X,
            _ => Viewport.Msaa.Msaa4X,
        };
        view.ScreenSpaceAA = quality == Quality.Low ? Viewport.ScreenSpaceAAEnum.Fxaa : Viewport.ScreenSpaceAAEnum.Disabled;
        view.Scaling3DScale = quality == Quality.Low ? 0.8f : 1;
        _daylight.SetQuality(quality);
        _view.SetQuality(quality);
        _car.RealMirrors = quality != Quality.Low;
    }
}
