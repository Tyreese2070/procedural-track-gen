using System.Globalization;
using Godot;
using TrackGen.Core.Generation;
using TrackGen.Core.Land;
using TrackGen.Core.Sound;
using TrackGen.Core.Storage;
using TrackGen.Core.Track;

namespace TrackGen.Game;

/// <summary>The side panel: weights, seed, view options and track facts.</summary>
public partial class ControlPanel : PanelContainer
{
    private readonly VBoxContainer _rows = new();
    private readonly ScrollContainer _scroll = new() { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
    private readonly LineEdit _seed = new() { PlaceholderText = "Seed", MaxLength = 40, SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly ProgressBar _busy = new() { Indeterminate = true, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 6) };
    private readonly Label _title = Ui.Text("", 18);
    private readonly Label _facts = Ui.Text("", 14, "c3c8cf");
    private readonly Label _note = Ui.Text("", 13, "ffb04a");
    private readonly Godot.Timer _wait = new() { OneShot = true, WaitTime = 0.35 };
    private readonly HSlider _length;
    private readonly HSlider _corners;
    private readonly HSlider _speed;
    private readonly HSlider _straights;
    private readonly HSlider _elevation;
    private readonly OptionButton _feature;
    private OptionButton? _terrain;
    private OptionButton? _voice;
    private readonly Button _spa;
    private readonly Button _save;
    private readonly Button _edit;
    private readonly Button _last;
    private readonly Dictionary<HSlider, Action> _relabel = [];

    public ControlPanel()
    {
        AddThemeStyleboxOverride("panel", Ui.PanelStyle());
        CustomMinimumSize = new Vector2(310, 0);
        _rows.AddThemeConstantOverride("separation", 6);
        // Small windows cannot show everything, so there it scrolls.
        var inner = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        inner.AddThemeConstantOverride("margin_right", 12);
        inner.AddChild(_rows);
        _scroll.AddChild(inner);
        _rows.MinimumSizeChanged += FitWindow;
        AddChild(_scroll);
        AddChild(_wait);
        _wait.Timeout += () => Changed?.Invoke();

        _rows.AddChild(Ui.Text("Track Generator", 20));
        var w = new TrackWeights();
        _length = AddSlider("Length", TrackWeights.MinLength, TrackWeights.MaxLength, 0.1, w.Length, v => $"{v:F1} km");
        _corners = AddSlider("Corners", TrackWeights.MinCorners, TrackWeights.MaxCorners, 1, w.Corners, v => $"{v:F0}");
        _speed = AddSlider("Corner speed", 0, 100, 5, w.Speed, v => v < 35 ? "Technical" : v > 65 ? "Fast" : "Mixed");
        _straights = AddSlider("Straights", 0, 100, 5, w.Straights, v => v < 35 ? "Short" : v > 65 ? "Long" : "Medium");
        _elevation = AddSlider("Elevation", 0, 100, 5, w.Elevation, v => v == 0 ? "Flat" : v < 35 ? "Gentle" : v > 65 ? "Hilly" : "Rolling");
        var feature = Ui.Choice("Special feature", TrackFeature.None, _ => Changed?.Invoke(), Describe);
        feature.TooltipText = "Something special that some real circuits are known for";
        _feature = feature.GetChildren().OfType<OptionButton>().Single();
        _rows.AddChild(feature);
        _spa = Ui.Button("Show real Spa", () => SpaPressed?.Invoke());
        _save = Ui.Button("Save track", () => SavePressed?.Invoke());
        _edit = Ui.Button("Edit track", () => EditPressed?.Invoke());
        _last = Ui.Button("Last edit", () => LastEditPressed?.Invoke());
        _last.TooltipText = "Opens the last track you edited, saved or not";
    }

    /// <summary>The seed or a weight changed, so the track needs generating again.</summary>
    public event Action? Changed;

    public event Action? NewTrack;

    public event Action? SpaPressed;

    public event Action? DrivePressed;

    public event Action? EditPressed;

    public event Action? TestPressed;

    public event Action? LastEditPressed;

    public event Action? SavePressed;

    public event Action? OpenPressed;

    public event Action<RoadColour>? ColourChanged;

    public event Action<bool>? LineToggled;

    public event Action<bool>? NumbersToggled;

    public event Action<Quality>? QualityChanged;

    public event Action<Terrain>? TerrainChanged;

    public event Action<TimeOfDay>? TimeChanged;

    public event Action<bool>? RumbleToggled;

    public event Action<bool>? TriggersToggled;

    public event Action<double>? LoudnessChanged;

    public event Action<EngineVoice>? VoiceChanged;

    public string Seed
    {
        get => _seed.Text.Trim();
        set => _seed.Text = value;
    }

    public TrackWeights Weights => new(Math.Round(_length.Value, 1), (int)_corners.Value, _speed.Value, _straights.Value, _elevation.Value, Feature);

    public TrackFeature Feature
    {
        get => (TrackFeature)_feature.Selected;
        set => _feature.Selected = (int)value;
    }

    /// <summary>Shows another choice without announcing a change.</summary>
    public Terrain Terrain
    {
        set => _terrain?.Selected = (int)value;
    }

    /// <summary>Shows another choice without announcing a change.</summary>
    public EngineVoice Voice
    {
        get => (EngineVoice)(_voice?.Selected ?? 0);
        set => _voice?.Selected = (int)value;
    }

    /// <summary>There is an automatically saved edit to go back to.</summary>
    public bool HasLastEdit
    {
        set => _last.Visible = value;
    }

    public override void _Ready()
    {
        GetViewport().SizeChanged += FitWindow;
        FitWindow();
    }

    public void SetBusy(bool busy) => _busy.Modulate = busy ? Colors.White : Colors.Transparent;

    public void Build(Quality quality, TimeOfDay time, Terrain terrain, bool hasSpa, bool rumble, bool triggers, double loudness, EngineVoice voice)
    {
        var seedRow = new HBoxContainer();
        seedRow.AddChild(Ui.Text("Seed"));
        seedRow.AddChild(_seed);
        _seed.TextSubmitted += _ =>
        {
            _seed.ReleaseFocus();
            Changed?.Invoke();
        };
        _rows.AddChild(seedRow);

        var create = Ui.Button("New track", () => NewTrack?.Invoke());
        create.AddThemeStyleboxOverride("normal", Ui.ButtonStyle("c93a3f"));
        create.AddThemeStyleboxOverride("hover", Ui.ButtonStyle("dd4a4f"));
        create.AddThemeStyleboxOverride("pressed", Ui.ButtonStyle("a92e33"));
        _rows.AddChild(create);
        _spa.Visible = hasSpa;
        _rows.AddChild(_spa);
        var files = new HBoxContainer();
        var open = Ui.Button("Open track", () => OpenPressed?.Invoke());
        _save.SizeFlagsHorizontal = open.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        files.AddChild(_save);
        files.AddChild(open);
        files.AddChild(_last);
        _rows.AddChild(files);
        var drive = Ui.Button("Drive", () => DrivePressed?.Invoke());
        drive.AddThemeStyleboxOverride("normal", Ui.ButtonStyle("2c7a4b"));
        drive.AddThemeStyleboxOverride("hover", Ui.ButtonStyle("359159"));
        drive.AddThemeStyleboxOverride("pressed", Ui.ButtonStyle("23633c"));
        _rows.AddChild(Ui.Pair(drive, _edit));
        var test = Ui.Button("Track test", () => TestPressed?.Invoke());
        test.TooltipText = "Drive and rate a fixed set of tracks, to help improve the generator";
        _rows.AddChild(test);
        _rows.AddChild(_busy);

        _title.AutowrapMode = _note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _note.Visible = false;
        _rows.AddChild(_title);
        _rows.AddChild(_facts);
        _rows.AddChild(_note);
        _rows.AddChild(new HSeparator());
        _rows.AddChild(Ui.Choice("Road colour", RoadColour.Tarmac, c => ColourChanged?.Invoke(c)));
        var around = Ui.Choice("Terrain", terrain, t => TerrainChanged?.Invoke(t));
        _terrain = around.GetChildren().OfType<OptionButton>().Single();
        _rows.AddChild(around);
        _rows.AddChild(Ui.Choice("Time of day", time, t => TimeChanged?.Invoke(t)));
        _rows.AddChild(Ui.Choice("Graphics", quality, q => QualityChanged?.Invoke(q)));
        _rows.AddChild(Ui.Slider("Sound", loudness, 0, 1, 0.05, v => LoudnessChanged?.Invoke(v)));
        var engine = Ui.Choice("Engine sound", voice, v => VoiceChanged?.Invoke(v));
        _voice = engine.GetChildren().OfType<OptionButton>().Single();
        _rows.AddChild(engine);
        _rows.AddChild(Ui.Pair(
            Ui.Check("Racing line", true, on => LineToggled?.Invoke(on)),
            Ui.Check("Corner numbers", true, on => NumbersToggled?.Invoke(on))));
        _rows.AddChild(Ui.Pair(
            Ui.Check("Vibration", rumble, on => RumbleToggled?.Invoke(on)),
            Ui.Check("Trigger effects", triggers, on => TriggersToggled?.Invoke(on))));
    }

    public void ShowFacts(Circuit t, bool real)
    {
        var lap = TimeSpan.FromSeconds(t.LapTime);
        _title.Text = t.Name;
        _facts.Text = string.Create(CultureInfo.InvariantCulture, $"""
            {t.Length / 1000:F2} km, {t.Corners.Count} corners
            Estimated lap {lap:m\:ss\.f}
            Average {t.AverageSpeed * 3.6:F0} km/h, top {t.TopSpeed * 3.6:F0} km/h
            Longest straight {t.LongestStraight:F0} m
            Likely overtaking spots: {t.OvertakingSpots}
            {t.HeightChange:F0} m high to low, slopes up to {Math.Max(t.SteepestClimb, -t.SteepestDrop) * 100:F0}%
            """);
        if (t.Weights is { Feature: not TrackFeature.None } w)
        {
            _facts.Text += $"\nSpecial feature: {Describe(w.Feature).ToLowerInvariant()}";
        }

        ShowNote(t.RelaxedCorners is int aimed ? $"{t.Weights?.Corners} corners did not fit, so it aimed for {aimed}." : "");
        _save.Disabled = !TrackFile.CanSave(t);
        _edit.Disabled = _save.Disabled;
        _edit.TooltipText = _edit.Disabled ? "The real Spa is only for looking at and driving" : "";
        _spa.Text = real ? "Back to generated track" : "Show real Spa";
    }

    /// <summary>Sets the seed and sliders to match an opened track, without generating anything.</summary>
    public void ShowRecipe(Circuit t)
    {
        if (t.Weights is not { } w)
        {
            return;
        }

        Seed = t.Seed;
        Feature = w.Feature;
        foreach (var (slider, value) in new[] { (_length, w.Length), (_corners, w.Corners), (_speed, w.Speed), (_straights, w.Straights), (_elevation, w.Elevation) })
        {
            slider.SetValueNoSignal(value);
            _relabel[slider]();
        }
    }

    public void ShowNote(string text)
    {
        _note.Text = text;
        _note.Visible = text.Length > 0;
        FitWindow();
    }

    private void FitWindow()
    {
        if (!IsInsideTree())
        {
            return;
        }

        const float Around = 60; // margins and the panel's own border
        _scroll.CustomMinimumSize = new Vector2(0, Math.Min(_rows.GetCombinedMinimumSize().Y, GetViewportRect().Size.Y - Around));
        ResetSize();
    }

    internal static string Describe(TrackFeature feature) => feature switch
    {
        TrackFeature.Crossover => "Bridge crossover",
        TrackFeature.BankedCorner => "Banked corner",
        TrackFeature.LongCorner => "Long corner",
        TrackFeature.OpeningCorner => "Opening last corner",
        _ => $"{feature}",
    };

    private HSlider AddSlider(string name, double min, double max, double step, double value, Func<double, string> describe)
    {
        var label = Ui.Text(name);
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var shown = Ui.Text(describe(value), 14, "9fb4d0");
        var head = new HBoxContainer();
        head.AddChild(label);
        head.AddChild(shown);

        var slider = new HSlider { MinValue = min, MaxValue = max, Step = step, Value = value, FocusMode = FocusModeEnum.None };
        slider.ValueChanged += v =>
        {
            shown.Text = describe(v);
            _wait.Start(); // wait for the slider to settle before generating
        };
        _relabel[slider] = () => shown.Text = describe(slider.Value);
        _rows.AddChild(head);
        _rows.AddChild(slider);
        return slider;
    }
}
