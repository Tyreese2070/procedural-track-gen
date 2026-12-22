using System.Globalization;
using Godot;
using TrackGen.Core.Generation;
using TrackGen.Core.Judging;

namespace TrackGen.Game;

/// <summary>The track test: the list of tracks to try, and the form to rate one. Works with mouse or controller.</summary>
public partial class TestPanel : PanelContainer
{
    private readonly VBoxContainer _rows = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly ScrollContainer _scroll = new() { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
    private readonly Label _note = Ui.Text("", 13, "ffb04a");

    public TestPanel()
    {
        AddThemeStyleboxOverride("panel", Ui.PanelStyle());
        CustomMinimumSize = new Vector2(500, 0);
        Visible = false;
        _rows.AddThemeConstantOverride("separation", 6);
        var inner = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        inner.AddThemeConstantOverride("margin_right", 12);
        inner.AddChild(_rows);
        _scroll.AddChild(inner);
        AddChild(_scroll);
        _rows.MinimumSizeChanged += FitWindow;
    }

    /// <summary>Drive this test track.</summary>
    public event Action<int>? DrivePressed;

    /// <summary>Open the form for this test track.</summary>
    public event Action<int>? RatePressed;

    public event Action<int, Rating>? Rated;

    public event Action? ListPressed;

    public event Action? ClosePressed;

    /// <summary>The form is open, rather than the list.</summary>
    public bool Rating { get; private set; }

    public override void _Ready() => GetViewport().SizeChanged += FitWindow;

    public void Say(string text)
    {
        _note.Text = text;
        _note.Visible = text.Length > 0;
    }

    public void ShowList(TestResult[] results)
    {
        Clear(rating: false);
        int rated = results.Count(r => r.Rating is not null);
        _rows.AddChild(Ui.Text($"Track test: {rated} of {results.Length} rated", 20));
        _rows.AddChild(Wrapped($"Drive about {TrackTest.LapsWanted} clean laps of each, then rate it. Stop early if a track is clearly bad. Everything is saved as you go."));

        var next = results.FirstOrDefault(r => r.Rating is null);
        Button first;
        if (next is not null)
        {
            first = Focusable(Ui.Button($"Drive track {next.Number}", () => DrivePressed?.Invoke(next.Number)));
            Paint(first, "2c7a4b", "359159");
        }
        else
        {
            _rows.AddChild(Ui.Text("All done, thank you!", 16, "3ecf6b"));
            first = Focusable(Ui.Button("Close", () => ClosePressed?.Invoke()));
        }

        _rows.AddChild(first);
        _rows.AddChild(_note);
        foreach (var r in results)
        {
            var name = Ui.Text($"{r.Number}. {Describe(r.Weights)}");
            var state = Ui.Text(Progress(r), 13, r.Rating is not null ? "3ecf6b" : r.Laps.Length > 0 ? "ffb04a" : "8b929c");
            var words = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            words.AddThemeConstantOverride("separation", 0);
            words.AddChild(name);
            words.AddChild(state);
            var row = new HBoxContainer();
            row.AddChild(words);
            row.AddChild(Focusable(Ui.Button("Drive", () => DrivePressed?.Invoke(r.Number))));
            var rate = Focusable(Ui.Button(r.Rating is null ? "Rate" : "Change", () => RatePressed?.Invoke(r.Number)));
            rate.Disabled = r.Laps.Length == 0 && r.Marks.Length == 0;
            row.AddChild(rate);
            _rows.AddChild(row);
        }

        if (next is not null)
        {
            _rows.AddChild(Focusable(Ui.Button("Close", () => ClosePressed?.Invoke())));
        }

        first.GrabFocus();
    }

    public void ShowForm(TestResult r)
    {
        Clear(rating: true);
        _rows.AddChild(Ui.Text($"Rate track {r.Number} of {TrackTest.Tracks.Count}", 20));
        _rows.AddChild(Wrapped(Laps(r)));
        if (r.Marks.Length > 0)
        {
            _rows.AddChild(Wrapped($"You marked: {string.Join(", ", r.Marks.Select(m => $"T{m.Corner} {(m.Liked ? "good" : "bad")}"))}"));
        }

        _rows.AddChild(_note);
        int score = r.Rating?.Score ?? 0;
        bool? again = r.Rating?.DriveAgain;
        var tags = new HashSet<string>(r.Rating?.Tags ?? []);

        _rows.AddChild(Ui.Text("How good is it to drive? (1 bad, 5 great)"));
        var first = Pick(["1", "2", "3", "4", "5"], score - 1, i => score = i + 1);
        _rows.AddChild(Ui.Text("Would you drive it again?"));
        Pick(["Yes", "No"], again is null ? -1 : again.Value ? 0 : 1, i => again = i == 0);
        AddTags("What was good?", TrackTest.GoodTags, tags);
        AddTags("What was bad?", TrackTest.BadTags, tags);

        int corners = r.Expected?.Corners.Length ?? 0;
        var best = Corner("Best corner", corners, r.Rating is null ? Favourite(r, liked: true) : r.Rating.BestCorner);
        var worst = Corner("Worst corner", corners, r.Rating is null ? Favourite(r, liked: false) : r.Rating.WorstCorner);
        var note = new LineEdit { PlaceholderText = "Anything else (optional)", MaxLength = 400, Text = r.Rating?.Note ?? "" };
        _rows.AddChild(note);

        var save = Focusable(Ui.Button("Save rating", () =>
        {
            if (score == 0 || again is null)
            {
                Say("Pick a score, and whether you would drive it again.");
                return;
            }

            int? Chosen(OptionButton list) => list.Selected > 0 ? list.Selected : null;
            Rated?.Invoke(r.Number, new Rating(score, again.Value, [.. TrackTest.GoodTags.Concat(TrackTest.BadTags).Where(tags.Contains)], Chosen(best), Chosen(worst), note.Text.Trim()));
        }));
        Paint(save, "2c7a4b", "359159");
        _rows.AddChild(save);
        _rows.AddChild(Ui.Pair(
            Focusable(Ui.Button("Keep driving", () => DrivePressed?.Invoke(r.Number))),
            Focusable(Ui.Button("Back to the list", () => ListPressed?.Invoke()))));
        first.GrabFocus();
    }

    private static string Time(double seconds) => TimeSpan.FromSeconds(seconds).ToString(@"m\:ss\.fff", CultureInfo.InvariantCulture);

    private static string Describe(TrackWeights w)
    {
        string text = string.Create(CultureInfo.InvariantCulture, $"{w.Length:F1} km, {w.Corners} corners");
        return w.Feature == TrackFeature.None ? text : $"{text}, {ControlPanel.Describe(w.Feature).ToLowerInvariant()}";
    }

    private static string Progress(TestResult r)
    {
        string laps = r.Laps.Length == 0 ? "Not driven yet" : $"{r.CleanLaps} clean {(r.CleanLaps == 1 ? "lap" : "laps")}{(r.BestTime is double best ? $", best {Time(best)}" : "")}";
        return r.Rating is { } rating ? $"Rated {rating.Score} of 5.  {laps}" : laps;
    }

    private static string Laps(TestResult r)
    {
        var lines = new List<string> { Progress(r with { Rating = null }) };
        var limits = r.Laps.SelectMany(l => l.Incidents).Where(i => i.Kind == IncidentKind.TrackLimits).GroupBy(i => i.Corner).OrderByDescending(g => g.Count()).ToArray();
        if (limits.Length > 0)
        {
            lines.Add($"Track limits: {string.Join(", ", limits.Take(6).Select(g => g.Count() > 1 ? $"T{g.Key} x{g.Count()}" : $"T{g.Key}"))}");
        }

        return string.Join("\n", lines);
    }

    /// <summary>The corner marked most often, as a first guess.</summary>
    private static int? Favourite(TestResult r, bool liked) =>
        r.Marks.Where(m => m.Liked == liked).GroupBy(m => m.Corner).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key;

    private static Label Wrapped(string text)
    {
        var label = Ui.Text(text, 14, "c3c8cf");
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        return label;
    }

    private static T Focusable<T>(T control)
        where T : Control
    {
        control.FocusMode = FocusModeEnum.All;
        if (control is Button button)
        {
            Paint(button, "2b323b", "3b4551");
            button.AddThemeStyleboxOverride("pressed", Ui.ButtonStyle("2f6fb5"));
            button.AddThemeStyleboxOverride("hover_pressed", Ui.ButtonStyle("3b80cb"));
            button.AddThemeStyleboxOverride("disabled", Ui.ButtonStyle("1c2026"));
        }

        return control;
    }

    private static void Paint(Button button, string normal, string hover)
    {
        button.AddThemeStyleboxOverride("normal", Ui.ButtonStyle(normal));
        button.AddThemeStyleboxOverride("hover", Ui.ButtonStyle(hover));
    }

    /// <summary>A row of buttons where one can be on. Returns the first.</summary>
    private Button Pick(string[] names, int chosen, Action<int> picked)
    {
        var (row, group) = (new HBoxContainer(), new ButtonGroup());
        for (int i = 0; i < names.Length; i++)
        {
            int at = i;
            var button = Focusable(Ui.Button(names[i], () => picked(at)));
            (button.ToggleMode, button.ButtonGroup, button.ButtonPressed) = (true, group, i == chosen);
            button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(button);
        }

        _rows.AddChild(row);
        return row.GetChild<Button>(0);
    }

    private void AddTags(string title, IReadOnlyList<string> names, HashSet<string> chosen)
    {
        _rows.AddChild(Ui.Text(title));
        var grid = new GridContainer { Columns = 2 };
        foreach (string name in names)
        {
            var box = Focusable(Ui.Button(name, () => { }));
            (box.ToggleMode, box.ButtonPressed) = (true, chosen.Contains(name));
            box.Toggled += on => _ = on ? chosen.Add(name) : chosen.Remove(name);
            box.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            grid.AddChild(box);
        }

        _rows.AddChild(grid);
    }

    private OptionButton Corner(string title, int count, int? chosen)
    {
        var list = Focusable(new OptionButton { CustomMinimumSize = new Vector2(130, 0) });
        list.AddItem("None");
        for (int i = 1; i <= count; i++)
        {
            list.AddItem($"T{i}");
        }

        list.Selected = chosen is int c && c <= count ? c : 0;
        var label = Ui.Text(title);
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var row = new HBoxContainer();
        row.AddChild(label);
        row.AddChild(list);
        _rows.AddChild(row);
        return list;
    }

    private void Clear(bool rating)
    {
        Rating = rating;
        Say("");
        foreach (var child in _rows.GetChildren())
        {
            _rows.RemoveChild(child);
            if (child != _note)
            {
                child.QueueFree();
            }
        }

        _scroll.ScrollVertical = 0;
    }

    private void FitWindow()
    {
        if (IsInsideTree())
        {
            _scroll.CustomMinimumSize = new Vector2(0, Math.Min(_rows.GetCombinedMinimumSize().Y, GetViewportRect().Size.Y - 60));
            ResetSize();
        }
    }
}
