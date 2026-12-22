using System.Globalization;
using Godot;
using TrackGen.Core.Generation;
using TrackGen.Core.Judging;
using TrackGen.Core.Storage;

namespace TrackGen.Game;

/// <summary>The track test: a fixed set of tracks to drive and rate, with every lap written down.</summary>
public partial class Main
{
    private const string TestHelp = "D-pad right or G: good corner    D-pad left or B: bad corner\n";

    private readonly TestPanel _testPanel = new() { Position = new Vector2(16, 16) };
    private TestFolder? _testFolder;
    private TestResult[] _results = [];
    private int? _trying;

    /// <summary>The test list or form is in use, so the normal panel and its keys are not.</summary>
    private bool Testing => _testFolder is not null;

    private TestResult Trying
    {
        get => _results[_trying!.Value - 1];
        set
        {
            _results[_trying!.Value - 1] = value;
            _testFolder!.Save(value, problem => Callable.From(() => _testPanel.Say($"Could not save: {problem}")).CallDeferred());
        }
    }

    private void BuildTest()
    {
        // Godot only lets the keyboard choose things unless it is told about the controller.
        foreach (var (action, button) in new[] { ("ui_accept", JoyButton.A), ("ui_cancel", JoyButton.B) })
        {
            var press = new InputEventJoypadButton { ButtonIndex = button, Device = -1 }; // -1 is any controller
            if (!InputMap.ActionHasEvent(action, press))
            {
                InputMap.ActionAddEvent(action, press);
            }
        }

        _panel.TestPressed += () => OpenTest(TrackFolder);
        _testPanel.DrivePressed += DriveTest;
        _testPanel.RatePressed += number =>
        {
            _trying = number;
            _testPanel.ShowForm(Trying);
        };
        _testPanel.Rated += (number, rating) =>
        {
            _trying = number;
            Trying = Trying with { Rating = rating };
            _testPanel.ShowList(_results);
        };
        _testPanel.ListPressed += () => _testPanel.ShowList(_results);
        _testPanel.ClosePressed += CloseTest;
        _screen.AddChild(_testPanel);
    }

    private void OpenTest(string folder)
    {
        var opened = new TestFolder(folder);
        try
        {
            _results = opened.Load();
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            Say($"Could not open the track test: {problem.Message}");
            return;
        }

        _testFolder = opened;
        ShowMode(driving: false);
        _testPanel.ShowList(_results);
    }

    private void CloseTest()
    {
        _testFolder?.Finish();
        (_testFolder, _trying, _drive.Recorder) = (null, null, null);
        GetViewport().GuiReleaseFocus();
        ShowMode(driving: false);
    }

    /// <summary>Loads a test track and starts driving it straight away.</summary>
    private void DriveTest(int number)
    {
        if (_testFolder is not { } folder)
        {
            return;
        }

        var test = TrackTest.Tracks[number - 1];
        string? saved = folder.SavedTrack(number);
        _trying = null;
        _testPanel.Say("Getting the track ready...");
        Show(
            cancel => saved is null ? TrackGenerator.Generate(test.Seed, test.Weights, cancel) : TrackFile.Load(saved),
            spa: false,
            shown: () => BeginTest(folder, number));
    }

    private void BeginTest(TestFolder folder, int number)
    {
        if (_testFolder != folder || _view.Model is not { } model)
        {
            return; // closed while it was loading
        }

        _panel.ShowRecipe(model.Track);
        try
        {
            folder.KeepTrack(number, model.Track);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            _testPanel.Say($"Could not save the track, so nothing would be recorded: {problem.Message}");
            return;
        }

        _trying = number;
        Trying = Trying with { Terrain = model.Track.Terrain, Expected = Expected.From(model.Track) };
        _testPanel.Say("");
        _drive.Recorder = new LapRecorder(model.Track);
        _drive.Recorder.LapDone += OnTestLap;
        ShowTestHeadline();
        StartDriving();
    }

    private void OnTestLap(RecordedLap lap)
    {
        Trying = Trying with { Laps = [.. Trying.Laps, lap] };
        ShowTestHeadline();
        if (lap.Finished)
        {
            string time = TimeSpan.FromSeconds(lap.Time).ToString(@"m\:ss\.fff", CultureInfo.InvariantCulture);
            int[] off = [.. lap.Incidents.Where(i => i.Kind == IncidentKind.TrackLimits).Select(i => i.Corner).Distinct()];
            _hud.Announce(lap.Valid
                ? $"{time}  clean lap"
                : $"{time}  does not count{(off.Length > 0 ? $": track limits at {string.Join(", ", off.Select(c => $"T{c}"))}" : "")}");
        }
    }

    private void ShowTestHeadline() =>
        _hud.Headline = $"Track {_trying} of {_results.Length}    {(Trying.CleanLaps >= TrackTest.LapsWanted
            ? "Enough clean laps: stop when you are ready to rate it"
            : $"Clean laps: {Trying.CleanLaps} of {TrackTest.LapsWanted}")}";

    private void MarkCorner(bool liked)
    {
        if (_trying is not null && _drive.Recorder is { } recorder)
        {
            var mark = recorder.MarkHere(liked);
            Trying = Trying with { Marks = [.. Trying.Marks, mark] };
            _hud.Announce($"T{mark.Corner} marked as {(liked ? "good" : "bad")}");
        }
    }

    /// <summary>From the form to the list, and from the list to the normal panel.</summary>
    private void BackInTest()
    {
        if (_testPanel.Rating)
        {
            _testPanel.ShowList(_results);
        }
        else
        {
            CloseTest();
        }
    }

    /// <summary>The driver chose to stop: ask what they thought.</summary>
    private void LeaveCar()
    {
        StopDriving();
        if (!Testing || _trying is null)
        {
            return;
        }

        if (Trying.Laps.Length > 0 || Trying.Marks.Length > 0)
        {
            _testPanel.ShowForm(Trying);
        }
        else
        {
            _testPanel.ShowList(_results);
        }
    }
}
