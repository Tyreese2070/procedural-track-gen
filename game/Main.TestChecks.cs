using Godot;
using TrackGen.Core.Judging;

namespace TrackGen.Game;

/// <summary>Automated check of the track test, using real key and button events.</summary>
public partial class Main
{
    private async Task CheckTesting(string folder)
    {
        void Report(string what, bool ok) => GD.Print($"{(ok ? "OK  " : "FAIL")} {what}");
        async Task Tap(InputEvent down, InputEvent up)
        {
            Input.ParseInputEvent(down);
            await Frames(3);
            Input.ParseInputEvent(up);
            await Frames(3);
        }

        Task Press(Key key) => Tap(
            new InputEventKey { PhysicalKeycode = key, Keycode = key, Pressed = true }, new InputEventKey { PhysicalKeycode = key, Keycode = key });
        Task Push(JoyButton button) => Tap(
            new InputEventJoypadButton { ButtonIndex = button, Pressed = true }, new InputEventJoypadButton { ButtonIndex = button });
        async Task Picture(string name)
        {
            await Frames(5);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(folder, name + ".png"));
        }

        async Task Until(Func<bool> done, int frames = 12000)
        {
            for (int i = 0; i < frames && !done(); i++)
            {
                await Frames(1);
            }
        }

        var before = _view.Model;
        OpenTest(folder);
        await Frames(3);
        Report("The list opens", _testPanel.Visible && !_panel.Visible && !_testPanel.Rating);
        await Press(Key.N);
        await Frames(20);
        Report("N does not replace the track", ReferenceEquals(before, _view.Model));
        await Picture("list");

        await Push(JoyButton.A);
        await Until(() => _drive.Active);
        Report("Cross drives the first track", _drive.Active && _trying == 1 && !_testPanel.Visible);
        _drive.Automatic = true;
        double lap = _view.Model!.Track.LapTime;
        await ToSignal(GetTree().CreateTimer(12), Godot.Timer.SignalName.Timeout);
        await Push(JoyButton.DpadRight);
        await Press(Key.B);
        await Press(Key.Tab);
        Report("Marks are kept, and Tab does not leave for editing", Trying.Marks is [{ Liked: true }, { Liked: false }] && _drive.Active);
        await Picture("driving");
        for (int i = 0; i < 20 && Trying.Laps.Length == 0; i++)
        {
            await ToSignal(GetTree().CreateTimer(lap * 0.08), Godot.Timer.SignalName.Timeout);
        }

        Report("A lap is recorded", Trying.Laps is [{ Finished: true, Valid: true, FromRest: true }]);
        await Picture("lap");
        await ToSignal(GetTree().CreateTimer(6), Godot.Timer.SignalName.Timeout);
        await Push(JoyButton.Start);
        Report("Options opens the form, and keeps the lap that was given up", _testPanel is { Visible: true, Rating: true } && !_drive.Active && Trying.Laps is [_, { Finished: false }]);

        // With the controller only: score 3, then down to "Yes".
        await Push(JoyButton.DpadRight);
        await Push(JoyButton.DpadRight);
        await Push(JoyButton.A);
        await Push(JoyButton.DpadDown);
        await Push(JoyButton.DpadLeft);
        await Push(JoyButton.A);
        await Push(JoyButton.DpadDown);
        await Push(JoyButton.A);
        await Picture("form");
        for (int i = 0; i < 20 && GetViewport().GuiGetFocusOwner() is not Button { Text: "Save rating" }; i++)
        {
            await Push(JoyButton.DpadDown);
        }

        await Push(JoyButton.A);
        Report($"The controller can rate a track ({_results[0].Rating})", _results[0].Rating is { Score: 3, DriveAgain: true, Tags.Length: 1 } && !_testPanel.Rating);
        await Picture("rated");
        await Push(JoyButton.B);
        Report("Circle closes the list", _panel.Visible && !_testPanel.Visible);
        var again = new TestFolder(folder).Load()[0];
        Report($"Everything is on disk ({again.ToJson().Length / 1024} KB)", again is { Laps.Length: 2, Marks.Length: 2, Rating.Score: 3, Expected.Corners.Length: > 5 } && new TestFolder(folder).SavedTrack(1) is not null);

        // Opening it again must bring back the very same track.
        OpenTest(folder);
        DriveTest(1);
        await Until(() => _drive.Active);
        Report("The saved track is used again", _drive.Active && Math.Abs(_view.Model!.Track.LapTime - again.Expected!.LapTime) < 1e-6);
        await Press(Key.Escape);
        CloseTest();
    }
}
